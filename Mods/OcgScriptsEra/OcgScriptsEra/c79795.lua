--79795 堕影霊衣の淫魔鏡 (Lewd Mirror of the Fallen Nekroz)
local s,id=GetID()
local SET_FALLEN_NEKROZ=SET_FALLEN_NEKROZ or 0xe80

function s.initial_effect(c)
	--① Ritual Summon 1 "Fallen Nekroz" Ritual Monster from hand/GY by Tributing 1 Female monster from hand/Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.rittg(false))
	e1:SetOperation(s.ritop(false))
	c:RegisterEffect(e1)
	--② GY Trigger: When opponent Special Summons, banish self + 1 Female card from GY; apply ① (can also Tribute from opponent's Deck/Extra Deck)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.gycon)
	e2:SetCost(s.gycost)
	e2:SetTarget(s.rittg(true))
	e2:SetOperation(s.ritop(true))
	c:RegisterEffect(e2)
end

function s.ritfilter(c,e,tp)
	return c:IsSetCard(SET_FALLEN_NEKROZ) and c:IsType(TYPE_RITUAL) and c:IsType(TYPE_MONSTER)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_RITUAL,tp,false,true)
end
function s.matfilter(c,rc)
	if c==rc or not c:IsType(TYPE_MONSTER) or not Era.IsFemale(c) then return false end
	if c:IsLocation(LOCATION_HAND) then return c:IsReleasableByEffect() end
	return c:IsAbleToGrave()
end
function s.has_pair(tp,e,includeOpp,excludeGroup)
	local rg=Duel.GetMatchingGroup(s.ritfilter,tp,LOCATION_HAND+LOCATION_GRAVE,0,excludeGroup,e,tp)
	if #rg==0 then return false end
	local locSelf=LOCATION_HAND+LOCATION_DECK
	local locOpp=includeOpp and (LOCATION_DECK+LOCATION_EXTRA) or 0
	for rc in aux.Next(rg) do
		if Duel.IsExistingMatchingCard(s.matfilter,tp,locSelf,locOpp,1,excludeGroup,rc) then
			return true
		end
	end
	return false
end

function s.rittg(includeOpp)
	return function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then
			return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and s.has_pair(tp,e,includeOpp,nil)
		end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_GRAVE)
	end
end
function s.ritop(includeOpp)
	return function(e,tp,eg,ep,ev,re,r,rp)
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local locSelf=LOCATION_HAND+LOCATION_DECK
		local locOpp=includeOpp and (LOCATION_DECK+LOCATION_EXTRA) or 0
		local rg=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.ritfilter),tp,LOCATION_HAND+LOCATION_GRAVE,0,nil,e,tp)
		rg=rg:Filter(function(rc) return Duel.IsExistingMatchingCard(s.matfilter,tp,locSelf,locOpp,1,nil,rc) end,nil)
		if #rg==0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local rc=rg:Select(tp,1,1,nil):GetFirst()
		if not rc then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
		local mat=Duel.SelectMatchingCard(tp,s.matfilter,tp,locSelf,locOpp,1,1,nil,rc)
		local mc=mat:GetFirst()
		if not mc then return end
		rc:SetMaterial(mat)
		local ok=true
		if mc:IsLocation(LOCATION_HAND) then
			Duel.ReleaseRitualMaterial(mat)
		else
			ok=Duel.SendtoGrave(mat,REASON_EFFECT+REASON_MATERIAL+REASON_RITUAL+REASON_RELEASE)>0
		end
		if ok then
			Duel.BreakEffect()
			if Duel.SpecialSummon(rc,SUMMON_TYPE_RITUAL,tp,tp,false,true,POS_FACEUP)>0 then
				rc:CompleteProcedure()
				if not includeOpp then
					local lock=Effect.CreateEffect(e:GetHandler())
					lock:SetType(EFFECT_TYPE_FIELD)
					lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
					lock:SetCode(EFFECT_CANNOT_ACTIVATE)
					lock:SetTargetRange(1,0)
					lock:SetValue(function(_,re2)
						local h=re2:GetHandler()
						return re2:IsActiveType(TYPE_MONSTER) and h:IsLocation(LOCATION_MZONE) and h:IsSummonLocation(LOCATION_EXTRA)
					end)
					lock:SetReset(RESET_PHASE+PHASE_END)
					Duel.RegisterEffect(lock,tp)
				end
			end
		end
	end
end

function s.gycon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(Card.IsControler,1,nil,1-tp)
end
function s.gycostfilter(c,e,tp,selfCard)
	if c==selfCard or not Era.IsFemale(c) or not c:IsAbleToRemoveAsCost() then return false end
	local ex=Group.FromCards(selfCard,c)
	return s.has_pair(tp,e,true,ex)
end
function s.gycost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return c:IsAbleToRemoveAsCost()
			and Duel.IsExistingMatchingCard(s.gycostfilter,tp,LOCATION_GRAVE,0,1,c,e,tp,c)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,s.gycostfilter,tp,LOCATION_GRAVE,0,1,1,c,e,tp,c)
	g:AddCard(c)
	Duel.Remove(g,POS_FACEUP,REASON_COST)
end
