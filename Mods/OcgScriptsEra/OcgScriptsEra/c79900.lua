-- Magical Silk Bedroom - Arcane Arts of Lewd Magic (79900)
local s,id=GetID()
local SET_SUCCUBUS_GIRL=SET_SUCCUBUS_GIRL or 0xe77
local SET_MAGICIAN_GIRL=SET_MAGICIAN_GIRL or 0x20a2
local NECTAR_ID=159850
local FUSION_MAT={[59850]=38033121,[59851]=56132807,[59852]=7198399,[59853]=34318086}

function s.initial_effect(c)
	-- ① Activation: optional search 1 Magician Girl monster or 1 Succubus Girl S/T (except self); Extra Deck lock
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCost(s.excost)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② Main Phase ignition: send 1st material from hand/field to GY, SS Succubus Girl Fusion not controlled & not summoned by this effect this turn, generate Sage's Nectar
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_FZONE)
	e2:SetCost(s.excost)
	e2:SetTarget(s.sptg)
	e2:SetOperation(s.spop)
	c:RegisterEffect(e2)
	-- ③ Destruction replacement: banish 2 Succubus Girl Spells from GY instead of effect destruction
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_CONTINUOUS+EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetCode(EFFECT_DESTROY_REPLACE)
	e3:SetRange(LOCATION_FZONE)
	e3:SetTarget(s.reptg)
	e3:SetOperation(s.repop)
	c:RegisterEffect(e3)
	Duel.AddCustomActivityCounter(id,ACTIVITY_SPSUMMON,s.counterfilter)
end

function s.counterfilter(c)
	return not c:IsSummonLocation(LOCATION_EXTRA) or c:IsSetCard(SET_SUCCUBUS_GIRL)
end
function s.excost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetCustomActivityCount(id,tp,ACTIVITY_SPSUMMON)==0 end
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

function s.thfilter(c)
	if not c:IsAbleToHand() then return false end
	if c:IsSetCard(SET_MAGICIAN_GIRL) and c:IsType(TYPE_MONSTER) then return true end
	return c:IsSetCard(SET_SUCCUBUS_GIRL) and c:IsType(TYPE_SPELL+TYPE_TRAP) and not c:IsCode(id)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	if Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	end
end

function s.matfilter(c,tp,sc,code)
	return c:IsCode(code) and c:IsAbleToGrave() and Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
end
function s.fusfilter(c,e,tp)
	local code=c:GetCode()
	local mat=FUSION_MAT[code]
	if not mat or not c:IsSetCard(SET_SUCCUBUS_GIRL) or not c:IsType(TYPE_FUSION) then return false end
	if Duel.GetFlagEffect(tp,799000+code)>0 then return false end
	if Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_ONFIELD,0,1,nil,code) then return false end
	if not c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,true,false) then return false end
	return Duel.IsExistingMatchingCard(s.matfilter,tp,LOCATION_HAND+LOCATION_MZONE,0,1,nil,tp,c,mat)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.fusfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_HAND+LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.hasfusion(c)
	return c:IsSetCard(SET_SUCCUBUS_GIRL) and c:IsType(TYPE_FUSION)
end
function s.hasdmgfusion(c)
	return c:IsCode(59850,59854) and c:IsType(TYPE_FUSION)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local fg=Duel.SelectMatchingCard(tp,s.fusfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp)
	local sc=fg:GetFirst()
	if not sc then return end
	local code=sc:GetCode()
	local mat=FUSION_MAT[code]
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local mg=Duel.SelectMatchingCard(tp,s.matfilter,tp,LOCATION_HAND+LOCATION_MZONE,0,1,1,nil,tp,sc,mat)
	if #mg==0 then return end
	local shortFlag=0
	if Duel.IsExistingMatchingCard(s.hasdmgfusion,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,1,nil) then
		shortFlag=2
	elseif Duel.IsExistingMatchingCard(s.hasfusion,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,1,nil) then
		shortFlag=1
	end
	if Duel.SendtoGrave(mg,REASON_EFFECT)>0 then
		Duel.RegisterFlagEffect(tp,799000+code,RESET_PHASE+PHASE_END,0,1)
		Era.Trigger(c,"bedroom",sc,shortFlag,sc,tp)
		if Duel.SpecialSummon(sc,SUMMON_TYPE_FUSION,tp,tp,true,false,POS_FACEUP)>0 then
			sc:CompleteProcedure()
			local tok=Duel.CreateToken(tp,NECTAR_ID)
			Duel.SendtoGrave(tok,REASON_EFFECT)
		end
	end
end

function s.repfilter(c)
	return c:IsSetCard(SET_SUCCUBUS_GIRL) and c:IsType(TYPE_SPELL) and c:IsAbleToRemove()
end
function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return c:IsReason(REASON_EFFECT) and not c:IsReason(REASON_REPLACE)
			and Duel.IsExistingMatchingCard(s.repfilter,tp,LOCATION_GRAVE,0,2,nil)
	end
	return Duel.SelectEffectYesNo(tp,c,96)
end
function s.repop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,s.repfilter,tp,LOCATION_GRAVE,0,2,2,nil)
	Duel.Remove(g,POS_FACEUP,REASON_EFFECT+REASON_REPLACE)
end
