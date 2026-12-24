-- 59456 Mimic of the Abyssal Womb (ミミック・オブ・アビサル・ウーム / 胎獄の擬態者)
local s,id=GetID()
local SET_WOMB_PRISON=SET_WOMB_PRISON or 0xe7e

function s.initial_effect(c)
	-- ① Special Summon from hand (Attack Position)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_SPSUMMON_PROC)
	e1:SetProperty(EFFECT_FLAG_UNCOPYABLE)
	e1:SetRange(LOCATION_HAND)
	e1:SetCondition(s.spcon)
	e1:SetOperation(s.spop)
	e1:SetValue(POS_FACEUP_ATTACK)
	c:RegisterEffect(e1)
	-- ② Recover 1 banished "Abyssal Womb" monster (excluding active Kantai monsters)
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SUMMON_SUCCESS)
	e2:SetCountLimit(1,id)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2b)
	-- ③ Special Summon from GY when another WombPrison or Female monster you control is sent to GY or banished
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY+EFFECT_FLAG_DAMAGE_STEP)
	e3:SetCode(EVENT_TO_GRAVE)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCountLimit(1,id+100000)
	e3:SetCondition(s.gycon)
	e3:SetTarget(s.gytg)
	e3:SetOperation(s.gyop)
	c:RegisterEffect(e3)
	local e3b=e3:Clone()
	e3b:SetCode(EVENT_REMOVE)
	c:RegisterEffect(e3b)
	-- ④ Once per turn battle/effect destruction protection for non-WombPrison Females and WombPrison Continuous Spells
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
	e4:SetRange(LOCATION_MZONE)
	e4:SetTargetRange(LOCATION_MZONE,0)
	e4:SetTarget(s.indtg1)
	e4:SetValue(s.indval)
	c:RegisterEffect(e4)
	local e4b=Effect.CreateEffect(c)
	e4b:SetType(EFFECT_TYPE_FIELD)
	e4b:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
	e4b:SetRange(LOCATION_MZONE)
	e4b:SetTargetRange(LOCATION_SZONE,0)
	e4b:SetTarget(s.indtg2)
	e4b:SetValue(s.indval)
	c:RegisterEffect(e4b)
end

function s.spcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	if Duel.GetFlagEffect(tp,id+300000)>0 or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return false end
	return Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==0 or Era.WombPrison.CanHandSummon(tp)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp,c)
	Duel.RegisterFlagEffect(tp,id+300000,RESET_PHASE+PHASE_END,0,1)
end

function s.thfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WOMB_PRISON) and c:IsType(TYPE_MONSTER)
		and c:IsAbleToHand() and not Era.WombPrison.IsKantaiBanished(c)
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_REMOVED,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_REMOVED)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_REMOVED,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end

function s.cfilter(c,tp)
	return c:IsPreviousLocation(LOCATION_MZONE) and c:IsPreviousControler(tp)
		and not c:IsCode(id) and (c:IsSetCard(SET_WOMB_PRISON) or Era.IsFemale(c))
end
function s.gycon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(s.cfilter,1,nil,tp)
end
function s.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end

function s.indtg1(e,c)
	return c:IsFaceup() and Era.IsFemale(c) and not c:IsSetCard(SET_WOMB_PRISON)
end
function s.indtg2(e,c)
	return c:IsFaceup() and c:IsSetCard(SET_WOMB_PRISON) and c:IsType(TYPE_SPELL) and c:IsType(TYPE_CONTINUOUS)
end
function s.indval(e,re,r,rp)
	if (r&(REASON_BATTLE+REASON_EFFECT))~=0 then
		return 1
	end
	return 0
end
