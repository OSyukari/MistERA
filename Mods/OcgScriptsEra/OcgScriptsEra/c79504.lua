--日蝕の孕神楽 (Eclipse of the Impregnating Kagura)
--JP 79504_日蝕の孕神楽.ERB
local s,id=GetID()
local OHIME=81260679
local SHRINE=79500

function s.initial_effect(c)
	aux.AddCodeList(c,OHIME,SHRINE)
	--① Ritual Summon banished "Ohime the Manifested Mikanko" (OATH 1 per turn)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_RELEASE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② GY Ignition (HOPT): banish self; add 1 "Lewd Shrine of the Hidden Rock-Cave" from Deck or GY to hand
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end

function s.ritfilter(c,e,tp)
	return c:IsFaceup() and c:IsCode(OHIME) and c:IsType(TYPE_RITUAL)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_RITUAL,tp,false,true)
end
function s.matfilter(c,rc)
	return c:IsCanBeRitualMaterial(rc) and c:IsReleasableByEffect() and c:GetRitualLevel(rc)>0
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local mg=Duel.GetRitualMaterial(tp)
		local rg=Duel.GetMatchingGroup(s.ritfilter,tp,LOCATION_REMOVED,0,nil,e,tp)
		for rc in aux.Next(rg) do
			local m=mg:Filter(s.matfilter,rc,rc)
			if m:CheckWithSumGreater(Card.GetRitualLevel,6,rc) and (Duel.GetLocationCount(tp,LOCATION_MZONE)>0 or m:IsExists(Card.IsLocation,1,nil,LOCATION_MZONE)) then
				return true
			end
		end
		return false
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_REMOVED)
end
function s.mikankofilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_MIKANKO)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local hasMikanko=Duel.IsExistingMatchingCard(s.mikankofilter,tp,LOCATION_MZONE,0,1,nil) and 1 or 0
	local mg=Duel.GetRitualMaterial(tp)
	local rg=Duel.GetMatchingGroup(s.ritfilter,tp,LOCATION_REMOVED,0,nil,e,tp)
	local valid=Group.CreateGroup()
	for rc in aux.Next(rg) do
		local m=mg:Filter(s.matfilter,rc,rc)
		if m:CheckWithSumGreater(Card.GetRitualLevel,6,rc) and (Duel.GetLocationCount(tp,LOCATION_MZONE)>0 or m:IsExists(Card.IsLocation,1,nil,LOCATION_MZONE)) then
			valid:AddCard(rc)
		end
	end
	if #valid==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=valid:Select(tp,1,1,nil):GetFirst()
	if not tc then return end
	local m=mg:Filter(s.matfilter,tc,tc)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local mat
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		mat=m:SelectWithSumGreater(tp,Card.GetRitualLevel,6,tc)
	else
		mat=m:FilterSelect(tp,Card.IsLocation,1,1,nil,LOCATION_MZONE)
		local lv=mat:GetFirst():GetRitualLevel(tc)
		if lv<6 then
			m:Sub(mat)
			local mat2=m:SelectWithSumGreater(tp,Card.GetRitualLevel,6-lv,tc)
			mat:Merge(mat2)
		end
	end
	if not mat or #mat==0 then return end
	tc:SetMaterial(mat)
	Duel.ReleaseRitualMaterial(mat)
	Duel.BreakEffect()
	if Duel.SpecialSummon(tc,SUMMON_TYPE_RITUAL,tp,tp,false,true,POS_FACEUP)>0 then
		tc:CompleteProcedure()
		--Mark as "Lewd-Fallen Mikanko Ohime" while preserving "Mikanko" setcode
		tc:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CLIENT_HINT,1,0,aux.Stringid(id,1))
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_ADD_SETCODE)
		e1:SetValue(SET_MIKANKO)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
		Era.Trigger(c,"ritual",tc,hasMikanko,nil,tp)
	end
end

function s.shrinefilter(c)
	return c:IsCode(SHRINE) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.shrinefilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.shrinefilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
