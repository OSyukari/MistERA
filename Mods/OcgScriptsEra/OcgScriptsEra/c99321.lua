--ファリシズムの洗礼 (Phallicism Baptism)
local s,id=GetID()
local SET_PHALLICISM=SET_PHALLICISM or 0xe7a
local COUNTER_FAITH=COUNTER_FAITH or 0x1e0c
local ERA_FLAG_PHA_SLAVE=ERA_FLAG_PHA_SLAVE or 0xe0fa
function s.initial_effect(c)
	--① Activate (shared HOPT): place 1 opp MZone/GY monster in S/T Zone as Phallicism Slave, then optional send 1 own non-Sacred-Phallus card to GY
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.sltg)
	e1:SetOperation(s.slop)
	c:RegisterEffect(e1)
	--② GY Quick Effect (shared HOPT): if you control Sacred Phallus, banish self & send 1 Phallicism from Deck to GY; +4 Faith Counters, optional send 1 opp Deck Female to GY
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_COUNTER+CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.gycon)
	e2:SetCost(s.gycost)
	e2:SetTarget(s.gytg)
	e2:SetOperation(s.gyop)
	c:RegisterEffect(e2)
end
function s.fortfilter(c) return c:IsFaceup() and c:IsCode(59904,159904) end
function s.fortsz(c) return c:IsFaceup() and c:IsCode(59904) end
function s.slfilter(c)
	return c:IsType(TYPE_MONSTER) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and not c:IsForbidden()
end
function s.sltg(e,tp,eg,ep,ev,re,r,rp,chk)
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	if e:GetHandler():IsLocation(LOCATION_HAND) then ft=ft-1 end
	if chk==0 then return ft>0 and Duel.IsExistingMatchingCard(s.slfilter,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,nil) end
end
function s.sendfilter(c) return not c:IsCode(59904,159904) and c:IsAbleToGrave() end
function s.slop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,s.slfilter,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,1,nil):GetFirst()
	if tc and Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		local e1=Effect.CreateEffect(c)
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
		tc:RegisterEffect(e1)
		tc:RegisterFlagEffect(ERA_FLAG_PHA_SLAVE,RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET,0,1)
		if Era.IsMale(tc) and not Era.IsFemale(tc) then
			Era.Trigger(c,"baptism_male",tc,0,c,tp)
		elseif Era.IsFemale(tc) then
			Era.Trigger(c,"baptism",tc,0,c,tp)
		end
		local sg=Duel.GetMatchingGroup(s.sendfilter,tp,LOCATION_ONFIELD,0,c)
		if #sg>0 and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
			local dg=sg:Select(tp,1,1,nil)
			Duel.SendtoGrave(dg,REASON_EFFECT)
		end
	end
end
function s.gycon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.fortfilter,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.decktgfilter(c) return c:IsSetCard(SET_PHALLICISM) and not c:IsCode(id) and c:IsAbleToGraveAsCost() end
function s.gycost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToRemoveAsCost()
		and Duel.IsExistingMatchingCard(s.decktgfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.Remove(c,POS_FACEUP,REASON_COST)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.decktgfilter,tp,LOCATION_DECK,0,1,1,nil)
	Duel.SendtoGrave(g,REASON_COST)
end
function s.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,nil,4,0,COUNTER_FAITH)
end
function s.oppfemfilter(c) return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToGrave() end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	local fg=Duel.GetMatchingGroup(s.fortsz,tp,LOCATION_SZONE,0,nil)
	if #fg>0 then
		local fc=#fg==1 and fg:GetFirst() or fg:Select(tp,1,1,nil):GetFirst()
		if fc then fc:AddCounter(COUNTER_FAITH,4) end
	end
	local og=Duel.GetMatchingGroup(s.oppfemfilter,tp,0,LOCATION_DECK,nil)
	if #og>0 and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local sg=og:Select(tp,1,1,nil)
		if #sg>0 then Duel.SendtoGrave(sg,REASON_EFFECT) end
	end
end
