--EcM Call (79727)
local s,id=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.hasEcm(tp)
	return Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsSetCard(SET_ECM) end,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.spfilter(c,e,tp)
	if not (c:IsType(TYPE_MONSTER) and Era.IsFemale(c)) then return false end
	if c:IsLocation(LOCATION_EXTRA) then
		return c:IsFaceup() and Era.GetLocationCountFromExFree(tp,tp,nil,c)>0
			and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
	end
	if c:IsLocation(LOCATION_REMOVED) and not c:IsFaceup() then return false end
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local oppLoc=s.hasEcm(tp) and LOCATION_GRAVE or 0
	if chk==0 then return Duel.IsExistingMatchingCard(s.spfilter,tp,
		LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA+LOCATION_GRAVE+LOCATION_REMOVED,oppLoc,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,PLAYER_ALL,
		LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA+LOCATION_GRAVE+LOCATION_REMOVED)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local oppLoc=s.hasEcm(tp) and LOCATION_GRAVE or 0
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.spfilter),tp,
		LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA+LOCATION_GRAVE+LOCATION_REMOVED,oppLoc,1,1,nil,e,tp)
	local tc=g:GetFirst()
	if not tc then return end
	if not Era.EcM.IsPendulum(tc) then
		Era.EcM.Rewrite(tc,tp,e:GetHandler())
	end
	if Era.SpecialSummonFromExFree(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.NotifyCards(tp,nil,{tc})
		Stage.Notify("duel:79727:call",tp,0,0,1,Era.OriginOwner(tc),Era.OriginCode(tc))
	end
end
