-- Lewd Abyss Script - Shooting Preparation (79809)
local s,id=GetID()
local SET_ERA_ABYSSACTOR=SET_ERA_ABYSSACTOR or 0xe70
local SET_ERA_ABYSSSCRIPT=SET_ERA_ABYSSSCRIPT or 0xe71
function s.initial_effect(c)
	-- ① Place 1 Female EraAbyssActor from Deck face-up in S/T Zone (or any Female from either Deck if opp controls a card); treat as AbyssActor & EraAbyssActor
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.tg1)
	e1:SetOperation(s.op1)
	c:RegisterEffect(e1)
	-- ② Destroyed by opponent's card effect while an EraAbyssActor card is on either field: Set any number of other EraAbyssScript S/T from Deck/GY (activatable this turn)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_DESTROYED)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.con2)
	e2:SetTarget(s.tg2)
	e2:SetOperation(s.op2)
	c:RegisterEffect(e2)
end
function s.plfilter(c,anyFemale)
	if not (c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and not c:IsForbidden()) then return false end
	return anyFemale or c:IsSetCard(SET_ERA_ABYSSACTOR)
end
function s.hasSTSpace(tp,c)
	if c:IsType(TYPE_PENDULUM) and (Duel.CheckLocation(tp,LOCATION_PZONE,0) or Duel.CheckLocation(tp,LOCATION_PZONE,1)) then
		return true
	end
	return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
end
function s.tg1(e,tp,eg,ep,ev,re,r,rp,chk)
	local anyFemale=Duel.GetFieldGroupCount(tp,0,LOCATION_ONFIELD)>0
	local oppLoc=anyFemale and LOCATION_DECK or 0
	if chk==0 then
		local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
		if e:GetHandler():IsLocation(LOCATION_HAND) then ft=ft-1 end
		if ft<=0 then return false end
		return Duel.IsExistingMatchingCard(s.plfilter,tp,LOCATION_DECK,oppLoc,1,nil,anyFemale)
	end
end
function s.op1(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local anyFemale=Duel.GetFieldGroupCount(tp,0,LOCATION_ONFIELD)>0
	local oppLoc=anyFemale and LOCATION_DECK or 0
	local g=Duel.GetMatchingGroup(s.plfilter,tp,LOCATION_DECK,oppLoc,nil,anyFemale)
	if #g==0 then return end
	if anyFemale then
		local og=g:Filter(Card.IsControler,nil,1-tp)
		if #og>0 then Duel.ConfirmCards(tp,og) end
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=g:Select(tp,1,1,nil):GetFirst()
	if anyFemale then Duel.ShuffleDeck(1-tp) end
	if not tc then return end
	local placed=false
	if tc:IsType(TYPE_PENDULUM) and (Duel.CheckLocation(tp,LOCATION_PZONE,0) or Duel.CheckLocation(tp,LOCATION_PZONE,1)) then
		placed=Duel.MoveToField(tc,tp,tp,LOCATION_PZONE,POS_FACEUP,true)
	elseif Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
		if Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
			local e0=Effect.CreateEffect(c)
			e0:SetCode(EFFECT_CHANGE_TYPE)
			e0:SetType(EFFECT_TYPE_SINGLE)
			e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e0:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
			e0:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
			tc:RegisterEffect(e0)
			placed=true
		end
	end
	if placed then
		if not tc:IsSetCard(SET_ABYSSACTOR) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_ADD_SETCODE)
			e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e1:SetValue(SET_ABYSSACTOR)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
		end
		if not tc:IsSetCard(SET_ERA_ABYSSACTOR) then
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_ADD_SETCODE)
			e2:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e2:SetValue(SET_ERA_ABYSSACTOR)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e2)
		end
		Era.Trigger(c,"prep",tc,150,tc,tp)
	end
end
function s.actorfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_ERA_ABYSSACTOR)
end
function s.con2(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsReason(REASON_EFFECT) and rp==1-tp
		and Duel.IsExistingMatchingCard(s.actorfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
end
function s.setfilter(c)
	return c:IsSetCard(SET_ERA_ABYSSSCRIPT) and c:IsType(TYPE_SPELL+TYPE_TRAP)
		and not c:IsCode(id) and c:IsSSetable()
end
function s.tg2(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.setfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
end
function s.op2(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	if ft<=0 then return end
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.setfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,nil)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local sg=g:Select(tp,1,math.min(ft,#g),nil)
	if #sg>0 and Duel.SSet(tp,sg)>0 then
		for tc in aux.Next(sg) do
			if tc:IsType(TYPE_QUICKPLAY) then
				local e1=Effect.CreateEffect(c)
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_QP_ACT_IN_SET_TURN)
				e1:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e1)
			elseif tc:IsType(TYPE_TRAP) then
				local e1=Effect.CreateEffect(c)
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_TRAP_ACT_IN_SET_TURN)
				e1:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e1)
			end
		end
	end
end
