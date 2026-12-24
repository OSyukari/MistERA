-- Pink Curtain of Lewd Magic - Seed Inheritance (79901)
local s,id=GetID()
local SET_SUCCUBUS_GIRL=SET_SUCCUBUS_GIRL or 0xe77
local NECTAR_ID=159850
local FUSION_MAT={[59850]=38033121,[59851]=56132807,[59852]=7198399,[59853]=34318086}

function s.initial_effect(c)
	-- ① Pay 1000 LP; send 1st material from Deck to GY, SS Succubus Girl Fusion not controlled, generate Sage's Nectar; Extra Deck lock
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCost(s.cost)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	Duel.AddCustomActivityCounter(id,ACTIVITY_SPSUMMON,s.counterfilter)
end

function s.counterfilter(c)
	return not c:IsSummonLocation(LOCATION_EXTRA) or c:IsSetCard(SET_SUCCUBUS_GIRL)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetCustomActivityCount(id,tp,ACTIVITY_SPSUMMON)==0
			and Duel.CheckLPCost(tp,1000)
	end
	Duel.PayLPCost(tp,1000)
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET+EFFECT_FLAG_OATH)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetReset(RESET_PHASE+PHASE_END)
	e1:SetTargetRange(1,0)
	e1:SetTarget(s.splimit)
	Duel.RegisterEffect(e1,tp)
end
function s.splimit(e,c)
	return c:IsLocation(LOCATION_EXTRA) and not c:IsSetCard(SET_SUCCUBUS_GIRL)
end

function s.matfilter(c,code)
	return c:IsCode(code) and c:IsAbleToGrave()
end
function s.fusfilter(c,e,tp)
	local code=c:GetCode()
	local mat=FUSION_MAT[code]
	if not mat or not c:IsSetCard(SET_SUCCUBUS_GIRL) or not c:IsType(TYPE_FUSION) then return false end
	if Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_ONFIELD,0,1,nil,code) then return false end
	if Duel.GetLocationCountFromEx(tp,tp,nil,c)<=0 then return false end
	if not c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,true,false) then return false end
	return Duel.IsExistingMatchingCard(s.matfilter,tp,LOCATION_DECK,0,1,nil,mat)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.fusfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.hasfusion(c)
	return c:IsSetCard(SET_SUCCUBUS_GIRL) and c:IsType(TYPE_FUSION)
end
function s.hasdmgfusion(c)
	return c:IsCode(59850,59854) and c:IsType(TYPE_FUSION)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local fg=Duel.SelectMatchingCard(tp,s.fusfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp)
	local sc=fg:GetFirst()
	if not sc then return end
	local mat=FUSION_MAT[sc:GetCode()]
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local mg=Duel.SelectMatchingCard(tp,s.matfilter,tp,LOCATION_DECK,0,1,1,nil,mat)
	if #mg==0 then return end
	local shortFlag=0
	if Duel.IsExistingMatchingCard(s.hasdmgfusion,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,1,nil) then
		shortFlag=2
	elseif Duel.IsExistingMatchingCard(s.hasfusion,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,1,nil) then
		shortFlag=1
	end
	if Duel.SendtoGrave(mg,REASON_EFFECT)>0 then
		Era.Trigger(c,"pink_curtain",sc,shortFlag,sc,tp)
		if Duel.SpecialSummon(sc,SUMMON_TYPE_FUSION,tp,tp,true,false,POS_FACEUP)>0 then
			sc:CompleteProcedure()
			local tok=Duel.CreateToken(tp,NECTAR_ID)
			Duel.SendtoGrave(tok,REASON_EFFECT)
		end
	end
end
