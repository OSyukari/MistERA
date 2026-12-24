--ファリシズム・マハメナ (Phallicism Mahamena)
local s,id=GetID()
local SET_PHALLICISM=SET_PHALLICISM or 0xe7a
local COUNTER_FAITH=COUNTER_FAITH or 0x1e0c
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,2,s.lcheck)
	--① On Link Summon: send 1 Phallicism card from hand to GY; draw 1
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetCondition(function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_LINK) end)
	e1:SetCost(s.drcost)
	e1:SetTarget(s.drtg)
	e1:SetOperation(s.drop)
	c:RegisterEffect(e1)
	--② Quick Effect: if you control Sacred Phallus & 2+ other Phallicism in GY & only SS'd Phallicism; send self to GY
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e2:SetCountLimit(1,id+100)
	e2:SetCondition(s.svcon)
	e2:SetCost(s.svcost)
	e2:SetTarget(s.svtg)
	e2:SetOperation(s.svop)
	c:RegisterEffect(e2)
	Duel.AddCustomActivityCounter(id,ACTIVITY_SPSUMMON,function(tc) return tc:IsSetCard(SET_PHALLICISM) end)
end
function s.lcheck(g,lc) return g:IsExists(Card.IsSetCard,1,nil,SET_PHALLICISM) end
function s.fortfilter(c) return c:IsFaceup() and c:IsCode(59904,159904) end
function s.fortsz(c) return c:IsFaceup() and c:IsCode(59904) end
function s.awakenfilter(c) return c:IsFaceup() and c:IsCode(159904) end
function s.drcfilter(c) return c:IsSetCard(SET_PHALLICISM) and c:IsAbleToGraveAsCost() end
function s.drcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.drcfilter,tp,LOCATION_HAND,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.drcfilter,tp,LOCATION_HAND,0,1,1,nil)
	Duel.SendtoGrave(g,REASON_COST)
end
function s.drtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDraw(tp,1) end
	Duel.SetTargetPlayer(tp)
	Duel.SetTargetParam(1)
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
end
function s.drop(e,tp,eg,ep,ev,re,r,rp)
	local p,d=Duel.GetChainInfo(0,CHAININFO_TARGET_PLAYER,CHAININFO_TARGET_PARAM)
	Duel.Draw(p,d,REASON_EFFECT)
end
function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_PHALLICISM) and c:IsType(TYPE_MONSTER) and not c:IsCode(id)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.svcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.fortfilter,tp,LOCATION_ONFIELD,0,1,nil)
		and Duel.GetCustomActivityCount(id,tp,ACTIVITY_SPSUMMON)==0
end
function s.svcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToGraveAsCost() end
	Duel.SendtoGrave(c,REASON_COST)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET+EFFECT_FLAG_OATH)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetTargetRange(1,0)
	e1:SetTarget(function(_,tc) return not tc:IsSetCard(SET_PHALLICISM) end)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
end
function s.svtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local ft=Duel.GetLocationCount(tp,LOCATION_MZONE)
		if e:GetHandler():GetSequence()<5 then ft=ft+1 end
		return ft>=2 and not Duel.IsPlayerAffectedByEffect(tp,59822133)
			and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_GRAVE,0,2,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,2,tp,LOCATION_GRAVE)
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
function s.trapsetfilter(c) return c:IsType(TYPE_TRAP) and c:IsSSetable() end
function s.trapaddfilter(c) return c:IsType(TYPE_TRAP) and c:IsAbleToHand() end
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
		if Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
			local tc=Duel.SelectMatchingCard(tp,s.trapsetfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil):GetFirst()
			if tc and Duel.SSet(tp,tc)>0 then
				local e1=Effect.CreateEffect(c)
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_TRAP_ACT_IN_SET_TURN)
				e1:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e1)
			end
		else
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local g=Duel.SelectMatchingCard(tp,s.trapaddfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
			if #g>0 then
				Duel.SendtoHand(g,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,g)
			end
		end
	end
	if branch==0 or branch==3 then
		if Duel.GetLocationCount(tp,LOCATION_MZONE)>=2 and not Duel.IsPlayerAffectedByEffect(tp,59822133) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local g=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_GRAVE,0,2,2,nil,e,tp)
			if #g==2 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP) end
		end
	end
end
