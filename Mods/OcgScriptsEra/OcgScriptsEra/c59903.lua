--ファリシズム・セラフ (Phallicism Seraph)
local s,id=GetID()
local SET_PHALLICISM=SET_PHALLICISM or 0xe7a
local COUNTER_FAITH=COUNTER_FAITH or 0x1e0c
function s.initial_effect(c)
	--① Destruction replacement for Sacred Phallus (from hand or field, HOPT)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e1:SetCode(EFFECT_DESTROY_REPLACE)
	e1:SetRange(LOCATION_HAND+LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.reptg)
	e1:SetValue(s.repval)
	e1:SetOperation(s.repop)
	c:RegisterEffect(e1)
	--② GY ignition: banish 1 card from hand/field except Seraph & Sacred Phallus; SS self, then optional recover 1 Phallicism from GY
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100)
	e2:SetCost(s.spcost)
	e2:SetTarget(s.sptg)
	e2:SetOperation(s.spop)
	c:RegisterEffect(e2)
	--③ Quick Effect: if you control Sacred Phallus, send self to GY; opponent chooses opp cannot activate S/T this turn OR public masturbation + 100 dmg + 1 Faith Counter
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_DAMAGE+CATEGORY_COUNTER)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_MZONE)
	e3:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e3:SetCountLimit(1,id+200)
	e3:SetCondition(s.fortcon)
	e3:SetCost(s.svcost)
	e3:SetOperation(s.svop)
	c:RegisterEffect(e3)
end
function s.fortfilter(c) return c:IsFaceup() and c:IsCode(59904,159904) end
function s.fortsz(c) return c:IsFaceup() and c:IsCode(59904) end
function s.awakenfilter(c) return c:IsFaceup() and c:IsCode(159904) end
function s.fortcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.fortfilter,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.repfilter(c,tp)
	return c:IsFaceup() and c:IsControler(tp) and c:IsOnField() and c:IsCode(59904,159904)
		and c:IsReason(REASON_BATTLE+REASON_EFFECT) and not c:IsReason(REASON_REPLACE)
end
function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToGrave() and eg:IsExists(s.repfilter,1,nil,tp) end
	return Duel.SelectEffectYesNo(tp,c,96)
end
function s.repval(e,c) return s.repfilter(c,e:GetHandlerPlayer()) end
function s.repop(e,tp,eg,ep,ev,re,r,rp)
	Duel.SendtoGrave(e:GetHandler(),REASON_EFFECT+REASON_REPLACE)
end
function s.cfilter(c,tp)
	return c:IsAbleToRemoveAsCost() and not c:IsCode(id,59904,159904)
		and (Duel.GetLocationCount(tp,LOCATION_MZONE)>0 or (c:IsLocation(LOCATION_MZONE) and c:GetSequence()<5))
end
function s.spcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.cfilter,tp,LOCATION_HAND+LOCATION_ONFIELD,0,1,nil,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,s.cfilter,tp,LOCATION_HAND+LOCATION_ONFIELD,0,1,1,nil,tp)
	Duel.Remove(g,POS_FACEUP,REASON_COST)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.recfilter(c)
	return c:IsSetCard(SET_PHALLICISM) and not c:IsCode(id) and c:IsAbleToHand()
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0 then
		if Duel.IsExistingMatchingCard(s.recfilter,tp,LOCATION_GRAVE,0,1,nil)
			and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local g=Duel.SelectMatchingCard(tp,s.recfilter,tp,LOCATION_GRAVE,0,1,1,nil)
			if #g>0 then
				Duel.SendtoHand(g,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,g)
			end
		end
	end
end
function s.svcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToGraveAsCost() end
	Duel.SendtoGrave(c,REASON_COST)
end
function s.calc_tier(tp)
	local ct=0
	local g=Duel.GetMatchingGroup(s.fortsz,tp,LOCATION_SZONE,0,nil)
	for tc in aux.Next(g) do ct=ct+tc:GetCounter(COUNTER_FAITH) end
	ct=ct+1
	if Duel.IsExistingMatchingCard(s.awakenfilter,tp,LOCATION_MZONE,0,1,nil) then ct=ct+20 end
	if Duel.GetFlagEffect(tp,79911)>0 then ct=ct+10 end
	if Duel.GetFlagEffect(tp,99320)>0 then ct=ct*2 end
	if ct>=20 then return 5 elseif ct>=10 then return 4 elseif ct>=5 then return 3 elseif ct>=2 then return 2 else return 1 end
end
function s.svop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local awakened=Duel.IsExistingMatchingCard(s.awakenfilter,tp,LOCATION_MZONE,0,1,nil)
	local branch
	if awakened then
		branch=3
	else
		local op=Duel.SelectOption(1-tp,aux.Stringid(id,0),aux.Stringid(id,1))
		branch=(op==0) and 1 or 0
	end
	local tier=s.calc_tier(tp)
	Era.Trigger(c,"service",nil,tier*10+branch,c,tp)
	if branch==1 or branch==3 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_FIELD)
		e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		e1:SetCode(EFFECT_CANNOT_ACTIVATE)
		e1:SetTargetRange(0,1)
		e1:SetValue(function(_,re) return re:IsHasType(EFFECT_TYPE_ACTIVATE) and re:IsActiveType(TYPE_SPELL+TYPE_TRAP) end)
		e1:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(e1,tp)
	end
	if branch==0 or branch==3 then
		Duel.Damage(1-tp,100,REASON_EFFECT)
		local fg=Duel.GetMatchingGroup(s.fortsz,tp,LOCATION_SZONE,0,nil)
		if #fg>0 then
			local fc=#fg==1 and fg:GetFirst() or fg:Select(tp,1,1,nil):GetFirst()
			if fc then fc:AddCounter(COUNTER_FAITH,1) end
		end
	end
end
