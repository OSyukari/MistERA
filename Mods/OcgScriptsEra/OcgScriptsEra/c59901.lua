--ファリシズム・ブロゥ (Phallicism Blow)
local s,id=GetID()
local SET_PHALLICISM=SET_PHALLICISM or 0xe7a
local COUNTER_FAITH=COUNTER_FAITH or 0x1e0c
function s.initial_effect(c)
	--① Hand ignition: send self to GY, place 1 Sacred Phallus from Extra Deck face-up in S/T Zone
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetCost(s.plcost)
	e1:SetTarget(s.pltg)
	e1:SetOperation(s.plop)
	c:RegisterEffect(e1)
	--② GY Quick Effect: if you control Sacred Phallus, SS self
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e2:SetCountLimit(1,id+100)
	e2:SetCondition(s.fortcon)
	e2:SetTarget(s.sptg)
	e2:SetOperation(s.spop)
	c:RegisterEffect(e2)
	--③ Quick Effect: if you control Sacred Phallus, send self to GY; opponent chooses banish all opp S/T OR blowjob + 100 dmg + 1 Faith Counter
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_REMOVE+CATEGORY_DAMAGE+CATEGORY_COUNTER)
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
function s.exfortfilter(c) return c:IsCode(59904) and not c:IsForbidden() end
function s.fortcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.fortfilter,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.plcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToGraveAsCost() end
	Duel.SendtoGrave(c,REASON_COST)
end
function s.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.exfortfilter,tp,LOCATION_EXTRA,0,1,nil) end
end
function s.plop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,s.exfortfilter,tp,LOCATION_EXTRA,0,1,1,nil):GetFirst()
	if tc and Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
		tc:RegisterEffect(e1)
		Era.Trigger(e:GetHandler(),"summon_fortress",nil,0,e:GetHandler(),tp)
	end
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP) end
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
		local rg=Duel.GetMatchingGroup(Card.IsAbleToRemove,tp,0,LOCATION_SZONE,nil)
		if #rg>0 then Duel.Remove(rg,POS_FACEUP,REASON_EFFECT) end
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
