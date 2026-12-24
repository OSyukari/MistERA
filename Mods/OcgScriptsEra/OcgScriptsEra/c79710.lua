--淫画の上塗り / 淫画的涂层 / Painting Overcoat
local s,id=GetID()
local PAINTING_MONSTERS={79701,79702,79703,79704,79705,99710}
function s.initial_effect(c)
	--① Send 1 face-up "Painting" card you control to GY; place 1 monster-summoning "Painting" S/T from Deck face-up in S/T Zone
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.acttg)
	e1:SetOperation(s.actop)
	c:RegisterEffect(e1)
	--② GY ignition: banish self + 1 monster-summoning Painting from your GY + 1 female monster from either GY; Fusion Summon 1 Painting Fusion
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.fustg)
	e2:SetOperation(s.fusop)
	c:RegisterEffect(e2)
end
function s.tgfilter(tc,tp,ft)
	return tc:IsFaceup() and tc:IsSetCard(SET_ERA_PAINTING) and tc:IsAbleToGrave()
		and (ft>0 or (tc:IsLocation(LOCATION_SZONE) and tc:GetSequence()<5))
end
function s.plfilter(tc,tp)
	return tc:IsSetCard(SET_ERA_PAINTING) and tc:IsType(TYPE_SPELL+TYPE_TRAP)
		and tc:IsCode(table.unpack(PAINTING_MONSTERS)) and not tc:IsForbidden()
		and tc:IsCanBePlacedOnField(tp)
end
function s.acttg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	if c:IsLocation(LOCATION_HAND) then ft=ft-1 end
	if chk==0 then return Duel.IsExistingMatchingCard(s.tgfilter,tp,LOCATION_ONFIELD,0,1,c,tp,ft)
		and Duel.IsExistingMatchingCard(s.plfilter,tp,LOCATION_DECK,0,1,nil,tp) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_ONFIELD)
end
function s.actop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tc=Duel.SelectMatchingCard(tp,s.tgfilter,tp,LOCATION_ONFIELD,0,1,1,c,tp,ft):GetFirst()
	if not tc or Duel.SendtoGrave(tc,REASON_EFFECT)==0 or not tc:IsLocation(LOCATION_GRAVE) then return end
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local pc=Duel.SelectMatchingCard(tp,s.plfilter,tp,LOCATION_DECK,0,1,1,nil,tp):GetFirst()
	if pc then
		Duel.MoveToField(pc,tp,tp,LOCATION_SZONE,POS_FACEUP,true)
	end
end
function s.pmfilter(tc)
	return tc:IsSetCard(SET_ERA_PAINTING) and tc:IsCode(table.unpack(PAINTING_MONSTERS)) and tc:IsAbleToRemove()
end
function s.femfilter(tc)
	return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc) and tc:IsAbleToRemove()
end
function s.exfilter(fc,e,tp)
	return fc:IsType(TYPE_FUSION) and fc:IsSetCard(SET_ERA_PAINTING)
		and Duel.GetLocationCountFromEx(tp,tp,nil,fc)>0
		and fc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
end
function s.fustg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.IsExistingMatchingCard(s.pmfilter,tp,LOCATION_GRAVE,0,1,c)
		and Duel.IsExistingMatchingCard(s.femfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,c)
		and Duel.IsExistingMatchingCard(s.exfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,2,PLAYER_ALL,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.fusop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local pm=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.pmfilter),tp,LOCATION_GRAVE,0,1,1,nil):GetFirst()
	if not pm then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local fem=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.femfilter),tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,pm):GetFirst()
	if not fem then return end
	local fname,forigin,fowner=fem:GetCode(),Era.OriginCode(fem),Era.OriginOwner(fem)
	local rg=Group.FromCards(pm,fem)
	if Duel.Remove(rg,POS_FACEUP,REASON_EFFECT)<2 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local fc=Duel.SelectMatchingCard(tp,s.exfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp):GetFirst()
	if not fc then return end
	if Duel.SpecialSummon(fc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then
		fc:CompleteProcedure()
		if fc:GetOriginalCode()==59710 and c59710 and c59710.ApplyCopy then
			c59710.ApplyCopy(fc,fname,forigin,fowner)
		end
	end
end
